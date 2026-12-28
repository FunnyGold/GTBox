using System.Buffers.Binary;

namespace GTBox.Core.Fonts;

/// <summary>
/// 极简 TrueType/OpenType 读取器：只做一件事——判断某个字符在字体里有没有字形（cmap 覆盖）。
/// 支持 sfnt（TTF/OTF）、TTC 集合（取第一个字体）、cmap format 4 / 12；也直接吃 Godot 导出 .fontdata（RSCC/RSRC 内嵌 sfnt，见 GodotFontData）。
/// 不做渲染、不解析 glyph 轮廓、不处理 WOFF/WOFF2（压缩字体返回 unknown）。
/// </summary>
public sealed class TrueTypeFont
{
    private readonly byte[] _data;
    private readonly int _cmapOffset;
    private readonly int _cmapLength;
    private readonly int _hmtxOffset;
    private readonly int _hmtxLength;
    private readonly int _numHMetrics;

    public string Path { get; }
    public string FamilyHint { get; private set; } = "";
    public int UnitsPerEm { get; private set; } = 1000;
    public int Ascender { get; private set; } = 800;
    public int Descender { get; private set; } = -200;
    public int LineGap { get; private set; }
    public bool HasHorizontalMetrics => _hmtxOffset > 0 && _hmtxLength >= 4 && _numHMetrics > 0;

    private TrueTypeFont(string path, byte[] data, int cmapOffset, int cmapLength,
        int headOffset, int hheaOffset, int hmtxOffset, int hmtxLength)
    {
        Path = path;
        _data = data;
        _cmapOffset = cmapOffset;
        _cmapLength = cmapLength;
        _hmtxOffset = hmtxOffset;
        _hmtxLength = hmtxLength;
        TryReadName();
        try
        {
            if (headOffset > 0 && headOffset + 20 <= data.Length)
            {
                var u = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(headOffset + 18, 2));
                if (u > 0) UnitsPerEm = u;
            }
            if (hheaOffset > 0 && hheaOffset + 36 <= data.Length)
            {
                Ascender = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(hheaOffset + 4, 2));
                Descender = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(hheaOffset + 6, 2));
                LineGap = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(hheaOffset + 8, 2));
                _numHMetrics = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(hheaOffset + 34, 2));
            }
        }
        catch { }
    }

    public static TrueTypeFont? Load(string path)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            if (GodotFontData.TryUnwrapFontData(data, out var sfnt, out _)) data = sfnt;
            if (data.Length < 12) return null;
            int faceOffset = 0;
            if (BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(0, 4)) == 0x74746366) // 'ttcf'
            {
            if (data.Length < 16) return null;
            var count = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8, 4));
            if (count == 0 || data.Length < 16) return null;
            faceOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12, 4));
            }
            if (faceOffset < 0 || faceOffset + 12 > data.Length) return null;
            var version = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(faceOffset, 4));
            if (version != 0x00010000 && version != 0x4F54544F && version != 0x74727565) return null; // 1.0 / OTTO / true

            int numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(faceOffset + 4, 2));
            int dir = faceOffset + 12;
            int cmapOffset = -1, cmapLength = 0, headOffset = -1, hheaOffset = -1, hmtxOffset = -1, hmtxLength = 0;
            for (int i = 0; i < numTables; i++)
            {
                int rec = dir + i * 16;
                if (rec + 16 > data.Length) return null;
                var tag = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec, 4));
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 8, 4));
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 12, 4));
                if (tag == 0x636D6170) { cmapOffset = offset; cmapLength = length; } // 'cmap'
                else if (tag == 0x68656164) headOffset = offset; // 'head'
                else if (tag == 0x68686561) hheaOffset = offset; // 'hhea'
                else if (tag == 0x686D7478) { hmtxOffset = offset; hmtxLength = length; } // 'hmtx'
            }
            if (cmapOffset <= 0 || cmapOffset + 4 > data.Length) return null;
            return new TrueTypeFont(path, data, cmapOffset, Math.Max(4, cmapLength),
                headOffset, hheaOffset, hmtxOffset, hmtxLength);
        }
        catch { return null; }
    }

    /// <summary>true=有字形；false=没有；null=无法判断（不支持的 cmap 格式）。</summary>
    public bool? HasGlyph(char c) => HasGlyph((int)c);

    /// <summary>按 Unicode 码点查询（支持增补平面 U+10000..U+10FFFF，由 cmap format 12 提供）。</summary>
    public bool? HasGlyph(int codepoint)
    {
        try
        {
            if (codepoint < 0 || codepoint > 0x10FFFF) return false;
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(_cmapOffset + 2, 2));
            int best = -1, bestScore = -1;
            for (int i = 0; i < numTables; i++)
            {
                int rec = _cmapOffset + 4 + i * 8;
                if (rec + 8 > _data.Length) break;
                int platform = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rec, 2));
                int encoding = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rec + 2, 2));
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(rec + 4, 4));
                int score = platform switch
                {
                    3 when encoding == 10 => 5,
                    3 when encoding == 1 => 4,
                    0 => 3,
                    _ => 0
                };
                if (score > bestScore) { bestScore = score; best = _cmapOffset + offset; }
            }
            if (best < 0 || best + 4 > _data.Length) return null;
            int format = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(best, 2));
            return format switch
            {
                4 => codepoint <= 0xFFFF ? LookupFormat4(best, codepoint) : false,
                12 => LookupFormat12(best, codepoint),
                6 => codepoint <= 0xFFFF ? LookupFormat6(best, codepoint) : false,
                _ => null
            };
        }
        catch { return null; }
    }

    /// <summary>查 cmap 得到 glyph id（format 4/6/12）；缺字/不支持返回 false。</summary>
    public bool TryGetGlyphId(int codepoint, out int glyphId)
    {
        glyphId = 0;
        if (codepoint < 0 || codepoint > 0x10FFFF) return false;
        try
        {
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(_cmapOffset + 2, 2));
            int best = -1, bestScore = -1;
            for (int i = 0; i < numTables; i++)
            {
                int rec = _cmapOffset + 4 + i * 8;
                if (rec + 8 > _data.Length) break;
                int platform = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rec, 2));
                int encoding = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rec + 2, 2));
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(rec + 4, 4));
                int score = platform switch { 3 when encoding == 10 => 5, 3 when encoding == 1 => 4, 0 => 3, _ => 0 };
                if (score > bestScore) { bestScore = score; best = _cmapOffset + offset; }
            }
            if (best < 0 || best + 4 > _data.Length) return false;
            return BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(best, 2)) switch
            {
                4 => codepoint <= 0xFFFF && TryGlyphFormat4(best, codepoint, out glyphId),
                12 => TryGlyphFormat12(best, codepoint, out glyphId),
                6 => codepoint <= 0xFFFF && TryGlyphFormat6(best, codepoint, out glyphId),
                _ => false,
            };
        }
        catch { return false; }
    }

    private bool TryGlyphFormat4(int sub, int c, out int glyphId)
    {
        glyphId = 0;
        int segCountX2 = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 6, 2));
        int endBase = sub + 14;
        int startBase = endBase + segCountX2 + 2;
        int deltaBase = startBase + segCountX2;
        int rangeBase = deltaBase + segCountX2;
        if (rangeBase + segCountX2 > _data.Length) return false;
        int segCount = segCountX2 / 2;
        for (int i = 0; i < segCount; i++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(endBase + i * 2, 2));
            if (c > end) continue;
            int start = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(startBase + i * 2, 2));
            if (c < start) return false;
            int delta = BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(deltaBase + i * 2, 2));
            int rangeOffsetPos = rangeBase + i * 2;
            int rangeOffset = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rangeOffsetPos, 2));
            if (rangeOffset == 0)
            {
                glyphId = (c + delta) & 0xFFFF;
                return glyphId != 0;
            }
            int glyphPos = rangeOffsetPos + rangeOffset + (c - start) * 2;
            if (glyphPos + 2 > _data.Length) return false;
            int glyph = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(glyphPos, 2));
            if (glyph == 0) return false;
            glyphId = (glyph + delta) & 0xFFFF;
            return glyphId != 0;
        }
        return false;
    }

    private bool TryGlyphFormat12(int sub, int c, out int glyphId)
    {
        glyphId = 0;
        long nGroups = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(sub + 12, 4));
        int basePos = sub + 16;
        for (int i = 0; i < nGroups; i++)
        {
            int p = basePos + i * 12;
            if (p + 12 > _data.Length) return false;
            long start = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p, 4));
            long end = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p + 4, 4));
            if (c < start || c > end) continue;
            long startGlyph = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p + 8, 4));
            long g = startGlyph + (c - start);
            if (g <= 0 || g > int.MaxValue) return false;
            glyphId = (int)g;
            return true;
        }
        return false;
    }

    private bool TryGlyphFormat6(int sub, int c, out int glyphId)
    {
        glyphId = 0;
        int first = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 6, 2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 8, 2));
        if (c < first || c >= first + count) return false;
        int pos = sub + 10 + (c - first) * 2;
        if (pos + 2 > _data.Length) return false;
        glyphId = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(pos, 2));
        return glyphId != 0;
    }

    /// <summary>返回 glyph 的 advance width（字体单位 unitsPerEm；glyph >= numberOfHMetrics 用最后一条 advance）。无 hmtx 返回 0。</summary>
    public int GetAdvanceWidth(int glyphId)
    {
        if (!HasHorizontalMetrics) return 0;
        try
        {
            int idx = Math.Clamp(glyphId, 0, _numHMetrics - 1);
            int pos = _hmtxOffset + idx * 4;
            if (pos + 2 > _data.Length || pos + 2 > _hmtxOffset + _hmtxLength) return 0;
            return BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(pos, 2));
        }
        catch { return 0; }
    }

    private bool? LookupFormat4(int sub, int c)
    {
        int segCountX2 = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 6, 2));
        int segCount = segCountX2 / 2;
        int endBase = sub + 14;
        int startBase = endBase + segCountX2 + 2;
        int deltaBase = startBase + segCountX2;
        int rangeBase = deltaBase + segCountX2;
        if (rangeBase + segCountX2 > _data.Length) return null;

        for (int i = 0; i < segCount; i++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(endBase + i * 2, 2));
            if (c > end) continue;
            int start = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(startBase + i * 2, 2));
            if (c < start) return false;
            int delta = BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(deltaBase + i * 2, 2));
            int rangeOffsetPos = rangeBase + i * 2;
            int rangeOffset = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(rangeOffsetPos, 2));
            if (rangeOffset == 0) return ((c + delta) & 0xFFFF) != 0;
            int glyphPos = rangeOffsetPos + rangeOffset + (c - start) * 2;
            if (glyphPos + 2 > _data.Length) return null;
            int glyph = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(glyphPos, 2));
            if (glyph == 0) return false;
            return ((glyph + delta) & 0xFFFF) != 0;
        }
        return false;
    }

    private bool? LookupFormat12(int sub, int c)
    {
        long nGroups = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(sub + 12, 4));
        int basePos = sub + 16;
        for (int i = 0; i < nGroups; i++)
        {
            int p = basePos + i * 12;
            if (p + 12 > _data.Length) return null;
            long start = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p, 4));
            long end = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p + 4, 4));
            if (c < start || c > end) continue;
            long startGlyph = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(p + 8, 4));
            return startGlyph + (c - start) != 0;
        }
        return false;
    }

    private bool? LookupFormat6(int sub, int c)
    {
        int first = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 6, 2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(sub + 8, 2));
        if (c < first || c >= first + count) return false;
        int pos = sub + 10 + (c - first) * 2;
        if (pos + 2 > _data.Length) return null;
        return BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(pos, 2)) != 0;
    }

    /// <summary>从 name 表里取字体名（尽力而为，取不到不影响覆盖判断）。</summary>
    private void TryReadName()
    {
        try
        {
            int face = FindFaceOffset(_data);
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(face + 4, 2));
            for (int i = 0; i < numTables; i++)
            {
                int rec = face + 12 + i * 16;
                var tag = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(rec, 4));
                if (tag != 0x6E616D65) continue; // 'name'
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(rec + 8, 4));
                int count = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(offset + 2, 2));
                int stringOffset = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(offset + 4, 2));
                for (int j = 0; j < count; j++)
                {
                    int p = offset + 6 + j * 12;
                    if (p + 12 > _data.Length) break;
                    int platform = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(p, 2));
                    int nameId = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(p + 6, 2));
                    int length = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(p + 8, 2));
                    int strOff = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(p + 10, 2));
                    if (nameId != 1) continue;
                    if (platform != 3 && FamilyHint.Length > 0) continue;
                    int start = offset + stringOffset + strOff;
                    if (start + length > _data.Length) break;
                    FamilyHint = (platform == 3
                        ? System.Text.Encoding.BigEndianUnicode.GetString(_data, start, length)
                        : System.Text.Encoding.ASCII.GetString(_data, start, length))
                        .Trim('\0', ' ');
                    if (platform == 3) return;
                }
                return;
            }
        }
        catch { }
    }

    private static int FindFaceOffset(byte[] data)
        => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(0, 4)) == 0x74746366 && data.Length >= 16
            ? (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12, 4))
            : 0;
}
